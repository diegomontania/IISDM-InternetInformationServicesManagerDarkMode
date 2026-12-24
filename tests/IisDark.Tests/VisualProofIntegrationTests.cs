using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class VisualProofIntegrationTests
    {
        public static void VisualProof_CombinedThemesWindowDialogAndChildren()
        {
            VisualRun run = RunVisualTest("combined");
            Dictionary<string, string> started = Single(
                run.Records,
                record => Event(record) == "control-bridge-started");
            Assert.AreEqual("visual", started["mode"]);
            Assert.AreEqual("combined", started["visualTrigger"]);
            Assert.AreEqual(0, WithEvent(run.Records, "control-bridge-error").Count);
            Assert.AreEqual(0, WithEvent(run.Records, "window-monitor-error").Count);

            Dictionary<string, string> main = Single(
                run.Records,
                record => Event(record) == "visual-summary"
                    && record["title"] == run.Report["visualTestMainTitle"]);
            Dictionary<string, string> dialog = Single(
                run.Records,
                record => Event(record) == "visual-summary"
                    && record["title"] == run.Report["visualTestDialogTitle"]);

            AssertVisualSummary(main, 8);
            AssertVisualSummary(dialog, 5);

            Dictionary<string, string> list = Single(
                run.Records,
                record => Event(record) == "visual-summary"
                    && record["controlType"] == "System.Windows.Forms.ListView");
            Assert.AreEqual("True", list["subclassInstalled"]);
            Assert.AreEqual("True", list["themeApplied"]);
            Assert.AreEqual("False", list["firstPaintBeforeTheme"]);
            Assert.AreEqual("False", list["firstEraseBeforeTheme"]);
            Assert.AreEqual("0", list["themeFailures"]);
            Assert.IsTrue(int.Parse(list["paintCount"]) > 0);

            List<Dictionary<string, string>> buttons = WithEvent(run.Records, "visual-summary")
                .Where(record => record["controlType"] == "System.Windows.Forms.Button")
                .ToList();
            Assert.AreEqual(3, buttons.Count, "Esperava os três botões do cenário.");
            foreach (Dictionary<string, string> button in buttons)
            {
                Assert.AreEqual("True", button["themeApplied"]);
                Assert.AreEqual("True", button["subclassInstalled"]);
                Assert.AreEqual("False", button["firstPaintBeforeTheme"]);
                Assert.AreEqual("False", button["firstEraseBeforeTheme"]);
            }

            Dictionary<string, string> stopped = Single(
                run.Records,
                record => Event(record) == "control-bridge-stopped");
            Assert.AreEqual("0", stopped["callbackErrors"]);
            Assert.AreEqual("0", stopped["callbacksInFlight"]);
            Assert.AreEqual("0", stopped["visualStatesRemaining"]);
            Assert.AreEqual("0", stopped["visualFirstPaintBeforeTheme"]);
            Assert.AreEqual("0", stopped["callWndHooksRemaining"]);
            Assert.AreEqual("0", stopped["messageHooksRemaining"]);
            Assert.IsTrue(int.Parse(stopped["visualThemesApplied"]) > 0);
            Assert.IsTrue(int.Parse(stopped["visualControlsThemed"]) > 0);
        }

        public static void VisualProof_MessagePointsShowTimingLimits()
        {
            VisualRun noCreate = RunVisualTest("nccreate");
            Assert.IsTrue(
                ControlSummaries(noCreate.Records).Any(state => state["themeApplied"] == "False"),
                "WM_NCCREATE deveria deixar Controls filhos sem tema.");
            Assert.IsTrue(
                ControlSummaries(noCreate.Records).Any(state => state["firstPaintBeforeTheme"] == "True"),
                "Sem tema em WM_NCCREATE, deveria haver primeira pintura antes do tema.");

            VisualRun create = RunVisualTest("create");
            Assert.IsTrue(
                ControlSummaries(create.Records)
                    .Where(state => state["controlType"] != "System.Windows.Forms.ListView")
                    .All(state => state["themeApplied"] == "True"),
                "WM_CREATE deveria cobrir os demais Controls do host.");

            VisualRun show = RunVisualTest("showwindow");
            Assert.IsTrue(
                ControlSummaries(show.Records).Any(state => state["themeApplied"] == "False"),
                "WM_SHOWWINDOW deveria deixar ao menos um Control sem tema.");

            VisualRun erase = RunVisualTest("erasebkgnd");
            Assert.IsTrue(
                ControlSummaries(erase.Records).Any(state => state["firstEraseBeforeTheme"] == "True"),
                "WM_ERASEBKGND deveria chegar depois do primeiro erase em alguns Controls.");

            VisualRun paint = RunVisualTest("paint");
            Assert.IsTrue(
                ControlSummaries(paint.Records).Any(state => state["firstPaintBeforeTheme"] == "True"),
                "WM_PAINT deveria chegar depois da primeira pintura em alguns Controls.");
            Assert.IsTrue(
                int.Parse(
                    Single(paint.Records, record => Event(record) == "control-bridge-stopped")[
                        "visualFirstPaintBeforeTheme"]) > 0);
        }

        private static void AssertVisualSummary(Dictionary<string, string> summary, int expectedTreeSize)
        {
            Assert.AreEqual("True", summary["subclassInstalled"]);
            Assert.AreEqual("True", summary["subclassInstallSuccess"]);
            Assert.AreEqual("False", summary["firstPaintBeforeTheme"]);
            Assert.AreEqual("False", summary["firstEraseBeforeTheme"]);
            Assert.AreEqual("True", summary["sawNcCreate"]);
            Assert.AreEqual("True", summary["sawCreate"]);
            Assert.AreEqual("True", summary["sawShowWindow"]);
            Assert.AreEqual("True", summary["sawEraseBkgnd"]);
            Assert.AreEqual("True", summary["themeApplied"]);
            Assert.AreEqual("WM_NCCREATE", summary["themeFirstAppliedMessage"]);
            Assert.AreEqual(expectedTreeSize.ToString(), summary["themeTreeSize"]);
            Assert.IsTrue(int.Parse(summary["paintCount"]) > 0);
            Assert.AreEqual("True", summary["completed"]);
            Assert.AreEqual("True", summary["removedInNcDestroy"]);
            Assert.AreEqual("0", summary["themeFailures"]);
            Assert.AreEqual("0", summary["callbackErrors"]);
        }

        private static IEnumerable<Dictionary<string, string>> ControlSummaries(
            List<Dictionary<string, string>> records)
        {
            return WithEvent(records, "visual-summary")
                .Where(record => !string.IsNullOrEmpty(record["controlType"]));
        }

        private static VisualRun RunVisualTest(string trigger)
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
                    "--visual-test",
                    out standardError,
                    "visual",
                    trigger);
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["visualTest"]);
                Assert.AreEqual("True", report["visualTestReady"]);
                Assert.AreEqual("True", report["visualTestDialogShown"]);
                Assert.AreEqual("True", report["visualTestDialogClosed"]);
                Assert.AreEqual("True", report["visualTestMainClosed"]);
                Assert.AreEqual("True", report["visualTestShutdown"]);
                Assert.AreEqual(string.Empty, report["visualTestError"]);
                return new VisualRun
                {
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

        private sealed class VisualRun
        {
            internal Dictionary<string, string> Report;
            internal List<Dictionary<string, string>> Records;
        }
    }
}
