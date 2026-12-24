using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class ControlBridgeIntegrationTests
    {
        public static void ControlBridge_LateResolvesControlsOnOwnerThread()
        {
            BridgeWindowRun run = RunBridgeWindowTest("late");
            Dictionary<string, string> report = run.Report;

            Dictionary<string, string> started = Single(
                run.Records,
                record => Event(record) == "control-bridge-started");
            Assert.AreEqual("late", started["mode"]);
            Assert.AreEqual(0, WithEvent(run.Records, "control-bridge-error").Count);
            Assert.AreEqual(0, WithEvent(run.Records, "window-monitor-error").Count);

            Dictionary<string, string> stopped = Single(
                run.Records,
                record => Event(record) == "control-bridge-stopped");
            Assert.AreEqual("0", stopped["callbackErrors"]);
            Assert.AreEqual("0", stopped["reentrantCallbacks"]);
            Assert.AreEqual("0", stopped["callbacksInFlight"]);
            Assert.AreEqual("0", stopped["messageHooksRemaining"]);
            Assert.AreEqual("0", stopped["probesRemaining"]);
            Assert.IsTrue(
                int.Parse(stopped["probeStatesRetained"]) > 0,
                "Estados de probes vivos deveriam ficar retidos para o WM_NCDESTROY.");
            Assert.IsTrue(
                WithEvent(run.Records, "control-probe-summary").Any(
                    summary => summary["retainedForNcDestroy"] == "True"),
                "Nenhum probe vivo foi retido para remoção no WM_NCDESTROY.");

            List<Dictionary<string, string>> installedHooks = WithEvent(
                run.Records,
                "control-message-hook-installed");
            Assert.IsTrue(installedHooks.Count >= 1, "Nenhum hook WH_GETMESSAGE foi instalado.");
            foreach (Dictionary<string, string> installed in installedHooks)
            {
                Assert.AreEqual("True", installed["success"]);
                Assert.IsTrue(
                    WithEvent(run.Records, "control-message-hook-removed").Any(
                        removed => removed["threadId"] == installed["threadId"]
                            && removed["success"] == "True"),
                    "Hook de mensagem não removido: " + installed["threadId"]);
            }

            string[] titles =
            {
                report["windowTestMainTitle"],
                report["windowTestOwnedTitle"],
                report["windowTestChildTitle"],
                report["windowTestSecondTitle"],
                report["windowTestSecondChildTitle"]
            };
            foreach (string title in titles)
            {
                Dictionary<string, string> classified = Single(
                    run.Records,
                    record => Event(record) == "window-classified"
                        && record["title"] == title
                        && record["classification"] == "winforms-control");
                Assert.AreEqual(classified["threadId"], classified["ownerThreadId"]);
                Assert.IsTrue(
                    classified["controlType"].StartsWith("System.Windows.Forms.", StringComparison.Ordinal),
                    "Tipo WinForms inesperado: " + classified["controlType"]);
                Assert.IsTrue(
                    classified["userPaint"] == "True" || classified["userPaint"] == "False",
                    "UserPaint não resolvido: " + classified["userPaint"]);
                Assert.IsTrue(classified["threadId"] != "0");
            }

            Assert.AreEqual(
                "False",
                Single(
                    run.Records,
                    record => Event(record) == "window-classified"
                        && record["title"] == report["windowTestMainTitle"])["isChild"]);
            Assert.AreEqual(
                "True",
                Single(
                    run.Records,
                    record => Event(record) == "window-classified"
                        && record["title"] == report["windowTestChildTitle"])["isChild"]);

            foreach (string title in new[]
            {
                report["windowTestMainTitle"],
                report["windowTestOwnedTitle"],
                report["windowTestChildTitle"]
            })
            {
                Dictionary<string, string> summary = Single(
                    run.Records,
                    record => Event(record) == "control-probe-summary" && record["title"] == title);
                Assert.AreEqual("owner-message", summary["installReason"]);
                Assert.AreEqual("True", summary["installSuccess"]);
                Assert.AreEqual("control", summary["discoveryResult"]);
                Assert.AreEqual("install", summary["firstResolution"]);
                Assert.AreEqual("True", summary["completedInSubclass"]);
                Assert.AreEqual("True", summary["removedInNcDestroy"]);
                Assert.AreEqual(summary["threadId"], summary["ownerThreadId"]);
                Assert.IsTrue(int.Parse(summary["messagesObserved"]) > 0);
                Assert.AreEqual(
                    title == report["windowTestChildTitle"] ? "True" : "False",
                    summary["isChild"],
                    "isChild incorreto no resumo: " + title);
            }

            foreach (Dictionary<string, string> summary in WithEvent(run.Records, "control-probe-summary"))
            {
                Assert.IsTrue(
                    int.Parse(summary["discoveryAttempts"]) <= 12,
                    "Mais de 12 tentativas de descoberta: " + summary["hwnd"]);
            }

            Assert.IsTrue(
                WithEvent(run.Records, "window-classified").Any(
                    record => record["classification"] == "native-top-level"
                        || record["classification"] == "native-child"),
                "Nenhuma janela nativa foi classificada.");
            Assert.IsTrue(
                WithEvent(run.Records, "window-classified").Any(
                    record => record["classification"] == "unidentified"),
                "Nenhum HWND WinForms ficou como não identificado.");
        }

        public static void ControlBridge_CreationInstallLosesChainAfterWinFormsWndProc()
        {
            BridgeWindowRun run = RunBridgeWindowTest("cbt");
            Dictionary<string, string> report = run.Report;
            Dictionary<string, string> started = Single(
                run.Records,
                record => Event(record) == "control-bridge-started");
            Assert.AreEqual("cbt", started["mode"]);
            Assert.AreEqual(0, WithEvent(run.Records, "control-bridge-error").Count);
            Assert.AreEqual(0, WithEvent(run.Records, "window-monitor-error").Count);

            foreach (string title in new[]
            {
                report["windowTestMainTitle"],
                report["windowTestOwnedTitle"],
                report["windowTestChildTitle"]
            })
            {
                Dictionary<string, string> summary = Single(
                    run.Records,
                    record => Event(record) == "control-probe-summary" && record["title"] == title);
                Assert.AreEqual("hcbt-create", summary["installReason"]);
                Assert.AreEqual("True", summary["installSuccess"]);
                Assert.AreEqual("1", summary["messagesObserved"]);
                Assert.AreEqual("False", summary["completedInSubclass"]);
                Assert.AreEqual("False", summary["removedInNcDestroy"]);
                Assert.AreEqual("subclass-lost", summary["discoveryResult"]);
                Assert.AreEqual("none", summary["firstResolution"]);
                Assert.IsTrue(summary["attemptedMessages"].Length > 0);
                Assert.AreEqual(
                    title == report["windowTestChildTitle"] ? "True" : "False",
                    summary["isChild"],
                    "isChild incorreto no resumo CBT: " + title);
            }

            Dictionary<string, string> childSummary = Single(
                run.Records,
                record => Event(record) == "control-probe-summary"
                    && record["title"] == report["windowTestChildTitle"]);
            Assert.IsTrue(
                childSummary["attemptedMessages"].Contains("WM_NCCREATE"),
                "A última mensagem do botão deveria ser WM_NCCREATE.");

            foreach (string title in new[]
            {
                report["windowTestMainTitle"],
                report["windowTestOwnedTitle"],
                report["windowTestChildTitle"]
            })
            {
                Assert.IsTrue(
                    WithEvent(run.Records, "window-classified").Any(
                        record => record["title"] == title && record["classification"] == "winforms-control"),
                    "A classificação posterior não encontrou o controle: " + title);
            }

            Dictionary<string, string> stopped = Single(
                run.Records,
                record => Event(record) == "control-bridge-stopped");
            Assert.AreEqual("0", stopped["callbackErrors"]);
            Assert.AreEqual("0", stopped["callbacksInFlight"]);
            Assert.AreEqual("0", stopped["probesRemaining"]);
        }

        public static void ControlBridge_FromHandleTimingReportsFirstMessage()
        {
            BridgeWindowRun run = RunBridgeWindowTest("timing");
            Dictionary<string, string> report = run.Report;
            Dictionary<string, string> started = Single(
                run.Records,
                record => Event(record) == "control-bridge-started");
            Assert.AreEqual("timing", started["mode"]);
            Assert.AreEqual(0, WithEvent(run.Records, "control-bridge-error").Count);
            Assert.AreEqual(0, WithEvent(run.Records, "window-monitor-error").Count);

            List<Dictionary<string, string>> installed = WithEvent(
                run.Records,
                "control-callwnd-hook-installed");
            Assert.IsTrue(installed.Count >= 1, "Nenhum hook WH_CALLWNDPROC foi instalado.");
            foreach (Dictionary<string, string> registration in installed)
            {
                Assert.AreEqual("True", registration["success"]);
                Assert.IsTrue(
                    WithEvent(run.Records, "control-callwnd-hook-removed").Any(
                        removed => removed["threadId"] == registration["threadId"]
                            && removed["success"] == "True"),
                    "Hook WH_CALLWNDPROC não removido: " + registration["threadId"]);
            }

            Dictionary<string, string> main = Single(
                run.Records,
                record => Event(record) == "fromhandle-timing-summary"
                    && record["title"] == report["windowTestMainTitle"]);
            Assert.AreEqual("control", main["resolution"]);
            Assert.AreEqual("WM_NCCREATE", main["firstSuccessMessage"]);
            Assert.AreEqual("System.Windows.Forms.Form", main["controlType"]);
            Assert.IsTrue(main["messageSequence"].Contains("WM_NCCREATE"));
            Assert.IsTrue(int.Parse(main["messagesObserved"]) >= 2);
            Assert.AreEqual("False", main["isChild"]);

            Dictionary<string, string> child = Single(
                run.Records,
                record => Event(record) == "fromhandle-timing-summary"
                    && record["title"] == report["windowTestChildTitle"]);
            Assert.AreEqual("control", child["resolution"]);
            Assert.IsTrue(child["firstSuccessMessage"] != "none");
            Assert.IsTrue(child["messageSequence"].Contains("WM_NCCREATE"));
            Assert.AreEqual("System.Windows.Forms.Button", child["controlType"]);
            Assert.AreEqual("True", child["isChild"]);

            Assert.IsTrue(
                WithEvent(run.Records, "fromhandle-timing-summary").Any(
                    record => record["resolution"] == "unresolved"),
                "Esperava HWND WindowsForms10 auxiliares sem Control.");

            Dictionary<string, string> stopped = Single(
                run.Records,
                record => Event(record) == "control-bridge-stopped");
            Assert.AreEqual("0", stopped["callbackErrors"]);
            Assert.AreEqual("0", stopped["callbacksInFlight"]);
            Assert.AreEqual("0", stopped["callWndHooksRemaining"]);
            Assert.AreEqual("0", stopped["messageHooksRemaining"]);
        }

        private static BridgeWindowRun RunBridgeWindowTest(string mode)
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
                    "--window-test",
                    out standardError,
                    mode);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["windowTest"]);
                Assert.AreEqual("True", report["windowTestReady"]);
                Assert.AreEqual("True", report["windowTestShutdown"]);
                Assert.AreEqual("True", report["windowTestSecondThreadExited"]);

                return new BridgeWindowRun
                {
                    RunId = runId,
                    Report = report,
                    Records = LogRecords.ForRun(runId)
                };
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

        private sealed class BridgeWindowRun
        {
            internal string RunId;
            internal Dictionary<string, string> Report;
            internal List<Dictionary<string, string>> Records;
        }
    }
}
