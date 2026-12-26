using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace IisDark.Tests
{
    internal static class ComplexControlsIntegrationTests
    {
        public static void ComplexControls_ThemeAndStateCoverage()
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
                    "--complex-controls-test",
                    out standardError,
                    "visual");
                Assert.AreEqual(0, exitCode, standardError);
                Dictionary<string, string> report = TestPaths.ReadKeyValueFile(reportPath);
                Assert.AreEqual("True", report["complexControlsTest"]);
                Assert.AreEqual("True", report["complexTestReady"]);
                Assert.AreEqual("True", report["complexTestMainClosed"]);
                Assert.AreEqual("True", report["complexTestShutdown"]);
                Assert.AreEqual(string.Empty, report["complexTestError"]);
                Assert.AreEqual(string.Empty, report["complexTestScreenshotError"]);

                Assert.AreEqual("True", report["complexTestListOwnerDraw"]);
                Assert.AreEqual("3", report["complexTestListItems"]);
                Assert.AreEqual("3", report["complexTestListColumns"]);
                Assert.AreEqual("1", report["complexTestListSelected"]);
                Assert.AreEqual("1", report["complexTestListSelectedIndex"]);
                Assert.AreEqual("1", report["complexTestListImages"]);
                Assert.AreEqual("OwnerDrawText", report["complexTestTreeDrawMode"]);
                Assert.AreEqual("True", report["complexTestTreeHotTracking"]);
                Assert.AreEqual("True", report["complexTestTreeExpanded"]);
                Assert.AreEqual("Sites", report["complexTestTreeSelected"]);

                Assert.AreEqual("False", report["complexTestGridHeadersVisual"]);
                Assert.AreEqual("FF1E1E1E", report["complexTestGridBackground"]);
                Assert.AreEqual("FF505056", report["complexTestGridLine"]);
                Assert.AreEqual("FF2D2D30", report["complexTestGridBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestGridFore"]);
                Assert.AreEqual("FF264F78", report["complexTestGridSelectionBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestGridSelectionFore"]);
                Assert.AreEqual("FF26262A", report["complexTestGridAlternatingBack"]);
                Assert.AreEqual("FF3A3A41", report["complexTestGridHeaderBack"]);
                Assert.AreEqual("FF2D2D30", report["complexTestPropertyBack"]);
                Assert.AreEqual("FF1E1E1E", report["complexTestPropertyViewBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestPropertyCategory"]);
                Assert.AreEqual("FF1E1E1E", report["complexTestPropertyCommandsBack"]);
                Assert.AreEqual("FF1E1E1E", report["complexTestPropertyHelpBack"]);
                Assert.AreEqual("FF505056", report["complexTestPropertyLine"]);

                Assert.AreEqual("OwnerDrawFixed", report["complexTestTabsDrawMode"]);
                Assert.AreEqual("1", report["complexTestTabsSelected"]);
                Assert.AreEqual("FF1E1E1E", report["complexTestTabPageBack"]);
                Assert.AreEqual("OwnerDrawFixed", report["complexTestComboDrawMode"]);
                Assert.AreEqual("Flat", report["complexTestComboFlatStyle"]);
                Assert.AreEqual("FF2D2D30", report["complexTestComboBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestComboFore"]);
                Assert.AreEqual("2", report["complexTestComboSelected"]);
                Assert.AreEqual("True", report["complexTestContextShown"]);
                Assert.AreEqual("IisDarkToolStripRenderer", report["complexTestContextRenderer"]);
                Assert.AreEqual("FF28282C", report["complexTestContextBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestContextItemFore"]);
                Assert.AreEqual("IisDarkToolStripRenderer", report["complexTestMenuRenderer"]);
                Assert.AreEqual("FF28282C", report["complexTestMenuBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestMenuItemFore"]);
                Assert.AreEqual("FF28282C", report["complexTestStatusBack"]);
                Assert.AreEqual("True", report["complexTestToolTipOwnerDraw"]);
                Assert.AreEqual("FF2D2D30", report["complexTestToolTipBack"]);
                Assert.AreEqual("FFEEEEEE", report["complexTestToolTipFore"]);
                Assert.AreEqual("True", report["complexTestImagePresent"]);
                Assert.AreEqual("FF56B2FF", report["complexTestLinkColor"]);
                Assert.AreEqual("IisDarkToolStripRenderer", report["complexTestNavRenderer"]);
                Assert.AreEqual("True", report["complexTestNavBackImage"]);
                Assert.AreEqual("True", report["complexTestNavForwardImage"]);
                Assert.AreEqual("FF8C8C92", report["complexTestDisabledLabelBrightest"]);
                Assert.AreEqual("FF8C8C92", report["complexTestDisabledButtonBrightest"]);
                Assert.AreEqual("FF8C8C92", report["complexTestDisabledTextBoxBrightest"]);
                Assert.AreEqual("0", report["complexTestDisabledButtonDarkPixels"]);
                Assert.AreEqual("0", report["complexTestDisabledCheckDarkPixels"]);
                Assert.IsTrue(
                    report["complexTestDisabledCheckNativeLayout"].StartsWith("True:"),
                    "O textBounds nativo do ButtonBase não foi encontrado.");
                Assert.IsTrue(
                    int.Parse(report["complexTestCheckedCheckAccentPixels"], CultureInfo.InvariantCulture) > 20,
                    "O CheckBox marcado não recebeu o glifo azul de destaque.");
                Assert.IsTrue(
                    int.Parse(report["complexTestCheckedRadioAccentPixels"], CultureInfo.InvariantCulture) > 20,
                    "O RadioButton marcado não recebeu o glifo azul de destaque.");
                Assert.IsTrue(
                    int.Parse(report["complexTestGroupBoxCaptionBrightPixels"], CultureInfo.InvariantCulture) > 20,
                    "O caption do GroupBox continuou escuro após o ForeColor ser sobrescrito.");
                Assert.IsTrue(
                    int.Parse(report["complexTestGroupHeaderLinePixels"], CultureInfo.InvariantCulture) > 30,
                    "A linha divisória do cabeçalho de grupo do ListView continua invisível.");

                double brightFraction = double.Parse(
                    report["complexTestScreenshotBrightFraction"],
                    CultureInfo.InvariantCulture);
                double meanLuma = double.Parse(
                    report["complexTestScreenshotMeanLuma"],
                    CultureInfo.InvariantCulture);
                Assert.IsTrue(
                    brightFraction < 0.08,
                    "O formulário de controles complexos deveria estar escuro; brightFraction="
                        + brightFraction.ToString(CultureInfo.InvariantCulture));
                Assert.IsTrue(
                    meanLuma < 70,
                    "Luminância média acima do esperado: "
                        + meanLuma.ToString(CultureInfo.InvariantCulture));

                List<Dictionary<string, string>> records = LogRecords.ForRun(runId);
                Assert.AreEqual(0, WithEvent(records, "control-bridge-error").Count);
                Assert.AreEqual(0, WithEvent(records, "window-monitor-error").Count);
                Dictionary<string, string> stopped = records.Last(
                    record => Event(record) == "control-bridge-stopped");
                Assert.AreEqual("0", stopped["callbackErrors"]);
                Assert.AreEqual("0", stopped["callbacksInFlight"]);
                Assert.AreEqual("0", stopped["messageHooksRemaining"]);
                Assert.AreEqual("0", stopped["callWndHooksRemaining"]);
                Assert.AreEqual("0", stopped["probesRemaining"]);
                Assert.AreEqual("0", stopped["visualStatesRemaining"]);

                AssertState(records, "System.Windows.Forms.ListView", "OwnerDraw", "Themed", "listview-ownerdraw");
                AssertState(records, "System.Windows.Forms.TreeView", "OwnerDraw", "Themed", "treeview-ownerdraw");
                AssertState(records, "System.Windows.Forms.DataGridView", "Properties", "Themed", "datagridview-styles");
                AssertState(records, "System.Windows.Forms.PropertyGrid", "Properties", "Themed", "propertygrid-palette");
                AssertState(records, "System.Windows.Forms.TabControl", "OwnerDraw", "Themed", "tabcontrol-ownerdraw-tabs");
                AssertState(records, "System.Windows.Forms.ComboBox", "Properties", "Themed", "combobox-ownerdraw-items");
                AssertState(records, "System.Windows.Forms.MenuStrip", "OwnerDraw", "Themed", "toolstrip-renderer");
                AssertState(records, "System.Windows.Forms.StatusStrip", "OwnerDraw", "Themed", "toolstrip-renderer");
                AssertState(records, "System.Windows.Forms.ContextMenuStrip", "OwnerDraw", "Themed", "toolstrip-renderer");

                foreach (Dictionary<string, string> state in records
                    .Where(record => Event(record) == "visual-summary"
                        && record.ContainsKey("controlType")
                        && record["controlType"].Length > 0))
                {
                    Assert.IsTrue(state["themeStrategy"].Length > 0, "Estratégia ausente.");
                    Assert.IsTrue(state["themeState"].Length > 0, "Estado ausente.");
                    Assert.IsTrue(state["themeStateReason"].Length > 0, "Motivo ausente.");
                    Assert.AreNotEqual("Failed", state["themeState"]);
                }
            }
            finally
            {
                TestPaths.DeleteDirectoryQuietly(reportDirectory);
            }
        }

        private static void AssertState(
            List<Dictionary<string, string>> records,
            string controlType,
            string strategy,
            string state,
            string reason)
        {
            Dictionary<string, string> record = records.FirstOrDefault(
                candidate => Event(candidate) == "visual-summary"
                    && candidate.ContainsKey("controlType")
                    && candidate["controlType"] == controlType);
            Assert.IsNotNull(record, "Sem visual-summary para " + controlType);
            Assert.AreEqual(strategy, record["themeStrategy"], "Estratégia de " + controlType);
            Assert.AreEqual(state, record["themeState"], "Estado de " + controlType);
            Assert.AreEqual(reason, record["themeStateReason"], "Motivo de " + controlType);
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
