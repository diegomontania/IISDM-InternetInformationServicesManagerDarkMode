using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class ThemeEngineIntegrationTests
    {
        public static void ThemeEngine_ClassifiesControlsAndThemesThoseAddedLater()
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
                    "--theme-engine-test",
                    out standardError,
                    "visual");
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["themeEngineTest"]);
                Assert.AreEqual("True", report["themeEngineTestReady"]);
                Assert.AreEqual("True", report["themeEngineTestMainClosed"]);
                Assert.AreEqual("True", report["themeEngineTestShutdown"]);
                Assert.AreEqual(string.Empty, report["themeEngineTestError"]);
                Assert.AreEqual("True", report["themeEngineTestLateTextFocused"]);

                Assert.AreEqual("FF2D2D30", report["themeEngineTestLateButtonImmediateBack"]);
                Assert.AreEqual("FF2D2D30", report["themeEngineTestLateButtonBack"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestLateButtonFore"]);
                Assert.AreEqual("Flat", report["themeEngineTestLateButtonFlatStyle"]);
                Assert.AreEqual("FF37373D", report["themeEngineTestLateButtonMouseOver"]);
                Assert.AreEqual("FF46464E", report["themeEngineTestLateButtonMouseDown"]);
                Assert.AreEqual("FF505056", report["themeEngineTestLateButtonBorder"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestLateButtonFore"]);
                Assert.AreEqual("FF343439", report["themeEngineTestLateTextBack"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestLateTextFore"]);
                Assert.AreEqual("FF2D2D30", report["themeEngineTestLateTextBackAfterBlur"]);
                Assert.AreEqual("FF264F78", report["themeEngineTestLateRichSelectionBack"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestLateRichSelectionColor"]);
                Assert.AreEqual("FF2D2D30", report["themeEngineTestLateComboBack"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestLateComboFore"]);
                Assert.AreEqual("Flat", report["themeEngineTestLateComboFlatStyle"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestLateLinkFore"]);
                Assert.AreEqual("FF56B2FF", report["themeEngineTestLateLinkColor"]);
                Assert.AreEqual("FFA0D2FF", report["themeEngineTestLateLinkActiveColor"]);
                Assert.AreEqual("FF82BBEF", report["themeEngineTestLateLinkVisitedColor"]);
                Assert.AreEqual("FF8C8C92", report["themeEngineTestLateLinkDisabledColor"]);
                Assert.AreEqual("FF8C8C92", report["themeEngineTestDisabledButtonFore"]);
                Assert.AreEqual("False", report["themeEngineTestDisabledButtonEnabled"]);
                Assert.AreEqual("FF1E1E1E", report["themeEngineTestLatePanelBack"]);
                Assert.AreEqual("FF1E1E1E", report["themeEngineTestLatePanelLabelBack"]);
                Assert.AreEqual("FF2D2D30", report["themeEngineTestLatePanelCheckBack"]);
                Assert.AreEqual("FF2D2D30", report["themeEngineTestLaterInPanelBack"]);
                Assert.AreEqual("FFEEEEEE", report["themeEngineTestInitialButtonFore"]);

                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Assert.AreEqual(0, WithEvent(records, "control-bridge-error").Count);
                Assert.AreEqual(0, WithEvent(records, "window-monitor-error").Count);
                List<Dictionary<string, string>> states = WithEvent(records, "visual-summary")
                    .Where(record => record.ContainsKey("controlType") && record["controlType"].Length > 0)
                    .ToList();
                Assert.IsTrue(states.Count > 8, "O cenário deveria produzir múltiplos estados de Control.");
                foreach (Dictionary<string, string> state in states)
                {
                    Assert.IsTrue(
                        "Properties OwnerDraw Subclassing CustomRender Unsupported Investigate Unprocessed"
                            .Contains(state["themeStrategy"]),
                        "Estratégia ausente ou inválida: " + state["themeStrategy"]);
                    Assert.IsTrue(
                        "Themed Partial Failed Unsupported Investigate Unprocessed"
                            .Contains(state["themeState"]),
                        "Estado ausente ou inválido: " + state["themeState"]);
                    Assert.IsTrue(
                        state["themeStateReason"].Length > 0,
                        "Motivo do estado ausente para " + state["controlType"]);
                }

                Dictionary<string, string> lateButton = Single(
                    records,
                    record => Event(record) == "visual-summary"
                        && Hwnd(record, report["themeEngineTestLateButtonHwnd"]));
                Assert.AreEqual("Properties", lateButton["themeStrategy"]);
                Assert.AreEqual("Themed", lateButton["themeState"]);
                Assert.AreEqual("standard-properties", lateButton["themeStateReason"]);
                Assert.AreEqual("True", lateButton["themeEventsAttached"]);
                Assert.AreEqual("True", lateButton["themeApplied"]);
                Assert.AreEqual("False", lateButton["firstPaintBeforeTheme"]);
                Assert.AreEqual("1", lateButton["themePropertyChanges"]);
                Assert.IsTrue(
                    string.Equals(
                        lateButton["parentHwnd"],
                        report["themeEngineTestMainHwnd"],
                        StringComparison.OrdinalIgnoreCase),
                    "O HWND pai do botão tardio deveria ser o da janela principal.");

                Dictionary<string, string> laterInPanel = Single(
                    records,
                    record => Event(record) == "visual-summary"
                        && Hwnd(record, report["themeEngineTestLaterInPanelHwnd"]));
                Assert.AreEqual("Properties", laterInPanel["themeStrategy"]);
                Assert.AreEqual("Themed", laterInPanel["themeState"]);
                Assert.AreEqual("True", laterInPanel["themeEventsAttached"]);
                Assert.AreEqual("True", laterInPanel["themeApplied"]);
                Assert.AreEqual("False", laterInPanel["firstPaintBeforeTheme"]);
                Assert.AreEqual("1", laterInPanel["themePropertyChanges"]);

                Dictionary<string, string> latePanel = Single(
                    records,
                    record => Event(record) == "visual-summary"
                        && Hwnd(record, report["themeEngineTestLatePanelHwnd"]));
                Assert.AreEqual("Properties", latePanel["themeStrategy"]);
                Assert.AreEqual("Themed", latePanel["themeState"]);
                Assert.AreEqual("True", latePanel["themeEventsAttached"]);
                Assert.AreEqual("True", latePanel["themeApplied"]);
                Assert.AreEqual("False", latePanel["firstPaintBeforeTheme"]);

                Dictionary<string, string> combo = Single(
                    records,
                    record => Event(record) == "visual-summary"
                        && Hwnd(record, report["themeEngineTestLateComboHwnd"]));
                Assert.AreEqual("Properties", combo["themeStrategy"]);
                Assert.AreEqual("Themed", combo["themeState"]);
                Assert.AreEqual("True", combo["themeApplied"]);

                Dictionary<string, string> richText = Single(
                    records,
                    record => Event(record) == "visual-summary"
                        && Hwnd(record, report["themeEngineTestLateRichTextHwnd"]));
                Assert.AreEqual("Properties", richText["themeStrategy"]);
                Assert.AreEqual("Partial", richText["themeState"]);
                Assert.AreEqual("complex-control-phase2", richText["themeStateReason"]);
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

        private static bool Hwnd(Dictionary<string, string> record, string expected)
        {
            string value;
            return record.TryGetValue("hwnd", out value)
                && string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }
    }
}
