using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class WindowMonitorIntegrationTests
    {
        public static void WindowMonitor_RecordsCbtCreateDestroyAndWinEvent()
        {
            string runId = Guid.NewGuid().ToString("N");
            string reportDirectory = TestPaths.CreateTemporaryDirectory();
            string reportPath = Path.Combine(reportDirectory, "report.txt");
            try
            {
                string standardError;
                int exitCode = RunWindowHost(runId, reportPath, out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Assert.IsTrue(File.Exists(reportPath), "O host WinForms não gravou o relatório.");

                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["windowTest"]);
                Assert.AreEqual("True", report["windowTestReady"], "WindowMonitor não ficou pronto.");
                Assert.AreEqual("True", report["windowTestShutdown"], "HookRuntime.Shutdown retornou false.");
                Assert.AreEqual("True", report["windowTestSecondThreadReady"]);
                Assert.AreEqual("True", report["windowTestSecondThreadClosed"]);
                Assert.AreEqual("True", report["windowTestSecondThreadExited"]);
                Assert.AreEqual(string.Empty, report["windowTestSecondThreadError"]);

                string pid = report["pid"];
                string mainTitle = report["windowTestMainTitle"];
                string ownedTitle = report["windowTestOwnedTitle"];
                string childTitle = report["windowTestChildTitle"];
                string secondTitle = report["windowTestSecondTitle"];
                string secondChildTitle = report["windowTestSecondChildTitle"];
                string postShutdownTitle = report["windowTestPostShutdownTitle"];
                string mainHwnd = report["windowTestMainHwnd"];
                string ownedHwnd = report["windowTestOwnedHwnd"];
                string childHwnd = report["windowTestChildHwnd"];
                string secondHwnd = report["windowTestSecondThreadFormHwnd"];
                string secondChildHwnd = report["windowTestSecondThreadChildHwnd"];

                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Assert.IsTrue(records.Count > 0, "Nenhum registro do monitor para o runId.");
                Assert.AreEqual(0, WithEvent(records, "window-monitor-error").Count);
                Assert.AreEqual(0, WithEvent(records, "hook-error").Count);
                foreach (Dictionary<string, string> created in WithEvent(records, "window-created"))
                {
                    if (created["source"] != "cbt")
                    {
                        continue;
                    }

                    Assert.AreEqual("True", created["metadataAvailable"], "Create CBT sem metadados: " + created["hwnd"]);
                    Assert.IsTrue(created["threadId"] != "0", "Create CBT sem TID: " + created["hwnd"]);
                    Assert.IsTrue(created["class"].Length > 0, "Create CBT sem classe: " + created["hwnd"]);
                }

                foreach (Dictionary<string, string> destroyed in WithEvent(records, "window-destroyed"))
                {
                    if (destroyed["source"] != "cbt")
                    {
                        continue;
                    }

                    Assert.AreEqual("True", destroyed["metadataAvailable"], "Destroy CBT sem metadados: " + destroyed["hwnd"]);
                    Assert.IsTrue(destroyed["threadId"] != "0", "Destroy CBT sem TID: " + destroyed["hwnd"]);
                }

                List<Dictionary<string, string>> started = WithEvent(records, "window-monitor-started");
                Assert.AreEqual(1, started.Count, "O monitor deveria iniciar uma única vez.");
                Assert.AreEqual("True", started[0]["winEventOutOfContext"]);

                Dictionary<string, string> winEventInstalled = Single(
                    records,
                    record => Event(record) == "winevent-hook-installed");
                Assert.AreEqual("True", winEventInstalled["success"]);
                Assert.AreEqual("True", winEventInstalled["outOfContext"]);
                Assert.AreEqual("0x8000", winEventInstalled["eventMin"]);
                Assert.AreEqual("0x8001", winEventInstalled["eventMax"]);
                Assert.AreEqual("True", Single(
                    records,
                    record => Event(record) == "winevent-hook-removed")["success"]);

                Dictionary<string, string> mainCreated = CreatedBy(records, "cbt", mainHwnd);
                Assert.AreEqual(mainTitle, mainCreated["title"]);
                Assert.AreEqual(pid, mainCreated["pid"]);
                Assert.IsTrue(mainCreated["class"].Length > 0, "Classe da janela principal vazia.");
                Assert.IsTrue(mainCreated["threadId"] != "0", "TID da janela principal é zero.");
                Assert.IsTrue(mainCreated["parent"].Length > 0, "Pai da janela principal ausente.");
                Assert.IsTrue(mainCreated["owner"].Length > 0, "Owner da janela principal ausente.");
                Assert.AreEqual("True", mainCreated["metadataAvailable"]);
                Assert.AreEqual("True", mainCreated["titleRetrieved"]);

                string mainThreadId = mainCreated["threadId"];
                Dictionary<string, string> ownedCreated = CreatedBy(records, "cbt", ownedHwnd);
                Assert.AreEqual(ownedTitle, ownedCreated["title"]);
                Assert.AreEqual(mainHwnd, ownedCreated["owner"], "Owner do formulário proprietário.");
                Assert.AreNotEqual(mainHwnd, ownedCreated["parent"]);

                Dictionary<string, string> childCreated = CreatedBy(records, "cbt", childHwnd);
                Assert.AreEqual(childTitle, childCreated["title"]);
                Assert.AreEqual(mainHwnd, childCreated["parent"], "Pai do controle filho.");
                Assert.AreEqual("0x0", childCreated["owner"]);

                Assert.IsTrue(
                    WithEvent(records, "window-created").Any(
                        record => record["source"] == "winevent" && Hwnd(record, mainHwnd)),
                    "Nenhum window-created por WinEvent para a janela principal.");
                Assert.IsTrue(
                    WithEvent(records, "window-destroyed").Any(
                        record => record["source"] == "winevent" && Hwnd(record, mainHwnd)),
                    "Nenhum window-destroyed por WinEvent para a janela principal.");

                Dictionary<string, string> mainDestroyed = DestroyedBy(records, "cbt", mainHwnd);
                Assert.AreEqual(mainTitle, mainDestroyed["title"]);
                Assert.AreEqual("True", mainDestroyed["metadataAvailable"]);
                Dictionary<string, string> childDestroyed = DestroyedBy(records, "cbt", childHwnd);
                Assert.AreEqual(childTitle, childDestroyed["title"]);
                Assert.AreEqual(mainHwnd, childDestroyed["parent"]);
                Dictionary<string, string> ownedDestroyed = DestroyedBy(records, "cbt", ownedHwnd);
                Assert.AreEqual(ownedTitle, ownedDestroyed["title"]);
                Assert.AreEqual(mainHwnd, ownedDestroyed["owner"]);

                Dictionary<string, string> secondCreated = Single(
                    records,
                    record => Event(record) == "window-created"
                        && record["source"] == "winevent"
                        && record["title"] == secondTitle);
                Assert.IsTrue(Hwnd(secondCreated, secondHwnd));
                string secondThreadId = secondCreated["threadId"];
                Assert.AreNotEqual(mainThreadId, secondThreadId, "A segunda UI deveria estar em outra thread.");

                Assert.IsFalse(
                    records.Any(
                        record => Event(record) == "window-created"
                            && record["source"] == "cbt"
                            && record["title"] == secondTitle),
                    "A primeira janela da segunda UI não deveria ter CBT (hook descoberto depois).");
                Dictionary<string, string> secondChildCreated = Single(
                    records,
                    record => Event(record) == "window-created"
                        && record["source"] == "cbt"
                        && record["title"] == secondChildTitle);
                Assert.AreEqual(secondThreadId, secondChildCreated["threadId"]);
                Assert.AreEqual(secondHwnd, secondChildCreated["parent"]);
                Assert.IsTrue(Hwnd(secondChildCreated, secondChildHwnd));

                List<Dictionary<string, string>> installed = WithEvent(records, "thread-hook-installed")
                    .Where(record => record["success"] == "True")
                    .ToList();
                Assert.IsTrue(installed.Count >= 2, "Esperava hooks em ao menos duas threads.");
                Assert.IsTrue(
                    installed.Any(record => record["threadId"] == mainThreadId && record["reason"] == "current-thread"),
                    "A thread corrente deveria receber o hook inicial.");
                Assert.IsTrue(
                    installed.Any(record => record["threadId"] == secondThreadId && record["reason"] == "window-discovered"),
                    "A segunda thread deveria receber o hook após ser descoberta.");

                List<Dictionary<string, string>> removed = WithEvent(records, "thread-hook-removed");
                foreach (Dictionary<string, string> registration in installed)
                {
                    string threadId = registration["threadId"];
                    Assert.IsTrue(
                        removed.Any(record => record["threadId"] == threadId && record["success"] == "True"),
                        "Hook não foi removido com sucesso para a thread " + threadId);
                }

                Dictionary<string, string> stopped = Single(
                    records,
                    record => Event(record) == "window-monitor-stopped");
                Assert.AreEqual("0", stopped["callbackErrors"]);
                Assert.AreEqual("0", stopped["reentrantCallbacks"]);
                Assert.AreEqual("0", stopped["droppedQueueFull"]);
                Assert.AreEqual("0", stopped["droppedAfterShutdown"]);
                Assert.AreEqual("0", stopped["remainingQueue"]);
                Assert.AreEqual(stopped["queued"], stopped["processed"]);

                Assert.IsFalse(
                    records.Any(record => record.Values.Any(value => value == postShutdownTitle)),
                    "Uma janela criada após o shutdown foi capturada.");
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        public static void WindowMonitor_StartsOnlyInDefaultAppDomain()
        {
            string runId = Guid.NewGuid().ToString("N");
            string reportDirectory = TestPaths.CreateTemporaryDirectory();
            string reportPath = Path.Combine(reportDirectory, "report.txt");
            try
            {
                string standardError;
                int exitCode = RunHost(runId, reportPath, "--second-domain", out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Assert.AreEqual(1, WithEvent(records, "window-monitor-started").Count);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        public static void WindowMonitor_RecordsRemovalAttemptForExitedThread()
        {
            string runId = Guid.NewGuid().ToString("N");
            string reportDirectory = TestPaths.CreateTemporaryDirectory();
            string reportPath = Path.Combine(reportDirectory, "report.txt");
            try
            {
                string standardError;
                int exitCode = RunHost(runId, reportPath, "--early-thread-test", out standardError);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["earlyThreadTest"]);
                Assert.AreEqual("True", report["earlyTestReady"]);
                Assert.AreEqual("True", report["earlyTestThreadExited"]);
                Assert.AreEqual("True", report["earlyTestShutdown"]);
                Assert.AreEqual(string.Empty, report["earlyTestError"]);

                string title = report["earlyTestTitle"];
                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Dictionary<string, string> created = Single(
                    records,
                    record => Event(record) == "window-created" && record["title"] == title);
                string threadId = created["threadId"];
                Assert.IsTrue(threadId != "0");
                Assert.IsTrue(
                    records.Any(
                        record => Event(record) == "thread-hook-installed"
                            && record["threadId"] == threadId
                            && record["success"] == "True"),
                    "O hook não foi instalado na thread que depois encerrou.");
                Assert.IsTrue(
                    records.Any(
                        record => Event(record) == "thread-hook-removed" && record["threadId"] == threadId),
                    "Não houve tentativa registrada de remover o hook da thread encerrada.");
                Assert.AreEqual(0, WithEvent(records, "window-monitor-error").Count);
                Dictionary<string, string> stopped = Single(
                    records,
                    record => Event(record) == "window-monitor-stopped");
                Assert.AreEqual("0", stopped["callbackErrors"]);
                Assert.AreEqual("0", stopped["callbacksInFlight"]);
                Assert.AreEqual("0", stopped["remainingQueue"]);
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        private static int RunWindowHost(string runId, string reportPath, out string standardError)
        {
            return RunHost(runId, reportPath, "--window-test", out standardError);
        }

        internal static int RunHost(
            string runId,
            string reportPath,
            string arguments,
            out string standardError,
            string controlBridgeMode = null,
            string visualTrigger = null)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = TestPaths.TestHostExecutable,
                Arguments = arguments,
                WorkingDirectory = TestPaths.TestHostDirectory,
                UseShellExecute = false,
                RedirectStandardError = true
            };
            startInfo.EnvironmentVariables["IISDARK_TESTHOST_REPORT"] = reportPath;
            startInfo.EnvironmentVariables["IISDARK_RUN_ID"] = runId;
            startInfo.EnvironmentVariables["APPDOMAIN_MANAGER_ASM"] = TestPaths.HookAssemblyFullName;
            startInfo.EnvironmentVariables["APPDOMAIN_MANAGER_TYPE"] = "IisDark.Hook.IisDarkDomainManager";
            if (controlBridgeMode == null)
            {
                startInfo.EnvironmentVariables.Remove("IISDARK_CONTROL_BRIDGE");
            }
            else
            {
                startInfo.EnvironmentVariables["IISDARK_CONTROL_BRIDGE"] = controlBridgeMode;
            }
            if (visualTrigger == null)
            {
                startInfo.EnvironmentVariables.Remove("IISDARK_VISUAL_TRIGGER");
            }
            else
            {
                startInfo.EnvironmentVariables["IISDARK_VISUAL_TRIGGER"] = visualTrigger;
            }

            using (Process process = Process.Start(startInfo))
            {
                Assert.IsNotNull(process);
                bool exited = process.WaitForExit(30000);
                if (!exited)
                {
                    try { process.Kill(); } catch { }
                    Assert.Fail("O host de janelas não terminou em 30 s.");
                }

                process.WaitForExit();
                standardError = process.StandardError.ReadToEnd();
                return process.ExitCode;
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

        private static Dictionary<string, string> CreatedBy(
            List<Dictionary<string, string>> records,
            string source,
            string hwnd)
        {
            return Single(
                records,
                record => Event(record) == "window-created"
                    && record["source"] == source
                    && Hwnd(record, hwnd));
        }

        private static Dictionary<string, string> DestroyedBy(
            List<Dictionary<string, string>> records,
            string source,
            string hwnd)
        {
            return Single(
                records,
                record => Event(record) == "window-destroyed"
                    && record["source"] == source
                    && Hwnd(record, hwnd));
        }

        private static string Event(Dictionary<string, string> record)
        {
            string value;
            return record.TryGetValue("event", out value) ? value : string.Empty;
        }

        private static bool Hwnd(Dictionary<string, string> record, string expected)
        {
            string value;
            return record.TryGetValue("hwnd", out value)
                && string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }
    }
}
