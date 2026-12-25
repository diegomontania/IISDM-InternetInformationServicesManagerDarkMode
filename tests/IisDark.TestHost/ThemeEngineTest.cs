using System;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IisDark.Hook;

namespace IisDark.TestHost
{
    internal static class ThemeEngineTest
    {
        internal static ThemeEngineTestReport Run(string runId)
        {
            string tag = string.IsNullOrEmpty(runId)
                ? Guid.NewGuid().ToString("N").Substring(0, 8)
                : runId;
            ThemeEngineTestReport result = new ThemeEngineTestReport
            {
                MainTitle = "IisDark Theme Engine Main " + tag
            };

            Form main = null;
            try
            {
                result.Ready = HookRuntime.WaitUntilReady(5000);
                main = new Form
                {
                    Text = result.MainTitle,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(120, 100),
                    ClientSize = new Size(600, 420),
                    BackColor = SystemColors.Control
                };
                Label initialLabel = new Label
                {
                    Text = "Controles iniciais",
                    AutoSize = true,
                    Location = new Point(20, 15)
                };
                Button initialButton = new Button
                {
                    Text = "Botão inicial",
                    Location = new Point(20, 45),
                    Size = new Size(150, 30)
                };
                TextBox initialText = new TextBox
                {
                    Text = "Texto inicial",
                    Location = new Point(20, 85),
                    Width = 240
                };
                main.Controls.Add(initialLabel);
                main.Controls.Add(initialButton);
                main.Controls.Add(initialText);
                main.Show();
                result.MainHwnd = main.Handle;
                PumpFor(700);

                Button lateButton = new Button
                {
                    Text = "Botão tardio",
                    Location = new Point(20, 130),
                    Size = new Size(150, 30)
                };
                main.Controls.Add(lateButton);
                result.LateButtonHwnd = lateButton.Handle;
                result.LateButtonImmediateBack = Hex(lateButton.BackColor);

                TextBox lateText = new TextBox
                {
                    Text = "Texto tardio",
                    Location = new Point(20, 170),
                    Width = 240
                };
                main.Controls.Add(lateText);
                result.LateTextHwnd = lateText.Handle;

                ComboBox lateCombo = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(280, 170),
                    Width = 160
                };
                lateCombo.Items.Add("Opção A");
                lateCombo.Items.Add("Opção B");
                lateCombo.SelectedIndex = 0;
                main.Controls.Add(lateCombo);
                result.LateComboHwnd = lateCombo.Handle;

                LinkLabel lateLink = new LinkLabel
                {
                    Text = "Link tardio",
                    AutoSize = true,
                    Location = new Point(280, 130)
                };
                main.Controls.Add(lateLink);
                result.LateLinkHwnd = lateLink.Handle;

                RichTextBox lateRichText = new RichTextBox
                {
                    Text = "Seleção de teste",
                    Location = new Point(280, 85),
                    Size = new Size(240, 32)
                };
                main.Controls.Add(lateRichText);
                result.LateRichTextHwnd = lateRichText.Handle;

                Button disabledButton = new Button
                {
                    Text = "Botão desabilitado",
                    Location = new Point(20, 210),
                    Size = new Size(180, 30)
                };
                main.Controls.Add(disabledButton);
                result.DisabledButtonHwnd = disabledButton.Handle;

                Panel latePanel = new Panel
                {
                    Location = new Point(20, 260),
                    Size = new Size(500, 120),
                    BackColor = SystemColors.Control
                };
                Label latePanelLabel = new Label
                {
                    Text = "Label do painel tardio",
                    AutoSize = true,
                    Location = new Point(12, 10)
                };
                CheckBox latePanelCheck = new CheckBox
                {
                    Text = "Check do painel tardio",
                    AutoSize = true,
                    Location = new Point(12, 36)
                };
                latePanel.Controls.Add(latePanelLabel);
                latePanel.Controls.Add(latePanelCheck);
                main.Controls.Add(latePanel);
                result.LatePanelHwnd = latePanel.Handle;
                result.LatePanelLabelHwnd = latePanelLabel.Handle;
                result.LatePanelCheckHwnd = latePanelCheck.Handle;
                PumpFor(300);

                TextBox laterInPanel = new TextBox
                {
                    Text = "Adicionado ao painel depois",
                    Location = new Point(12, 70),
                    Width = 280
                };
                latePanel.Controls.Add(laterInPanel);
                result.LaterInPanelHwnd = laterInPanel.Handle;
                PumpFor(300);

                disabledButton.Enabled = false;
                PumpFor(150);

                main.Activate();
                lateText.Focus();
                lateText.Select(0, 4);
                PumpFor(200);
                result.LateTextBack = Hex(lateText.BackColor);
                result.LateTextFore = Hex(lateText.ForeColor);
                result.LateTextFocused = lateText.Focused;

                lateRichText.Focus();
                lateRichText.Select(0, 4);
                PumpFor(200);
                result.LateTextBackAfterBlur = Hex(lateText.BackColor);

                result.LateButtonBack = Hex(lateButton.BackColor);
                result.LateButtonFore = Hex(lateButton.ForeColor);
                result.LateButtonFlatStyle = lateButton.FlatStyle.ToString();
                result.LateButtonMouseOver = Hex(lateButton.FlatAppearance.MouseOverBackColor);
                result.LateButtonMouseDown = Hex(lateButton.FlatAppearance.MouseDownBackColor);
                result.LateButtonBorder = Hex(lateButton.FlatAppearance.BorderColor);
                result.LateRichSelectionBack = Hex(lateRichText.SelectionBackColor);
                result.LateRichSelectionColor = Hex(lateRichText.SelectionColor);
                result.LateComboBack = Hex(lateCombo.BackColor);
                result.LateComboFore = Hex(lateCombo.ForeColor);
                result.LateComboFlatStyle = lateCombo.FlatStyle.ToString();
                result.LateLinkFore = Hex(lateLink.ForeColor);
                result.LateLinkColor = Hex(lateLink.LinkColor);
                result.LateLinkActiveColor = Hex(lateLink.ActiveLinkColor);
                result.LateLinkVisitedColor = Hex(lateLink.VisitedLinkColor);
                result.LateLinkDisabledColor = Hex(lateLink.DisabledLinkColor);
                result.DisabledButtonFore = Hex(disabledButton.ForeColor);
                result.DisabledButtonEnabled = disabledButton.Enabled;
                result.LatePanelBack = Hex(latePanel.BackColor);
                result.LatePanelLabelBack = Hex(latePanelLabel.BackColor);
                result.LatePanelCheckBack = Hex(latePanelCheck.BackColor);
                result.LaterInPanelBack = Hex(laterInPanel.BackColor);
                result.InitialButtonFore = Hex(initialButton.ForeColor);

                main.Close();
                PumpFor(300);
                result.MainClosed = true;
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }
            finally
            {
                try
                {
                    if (main != null)
                    {
                        main.Dispose();
                    }
                }
                catch
                {
                }

                try
                {
                    result.Shutdown = HookRuntime.Shutdown(5000);
                }
                catch
                {
                }
            }

            return result;
        }

        private static string Hex(Color color)
        {
            return color.ToArgb().ToString("X8");
        }

        private static void PumpFor(int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
    }

    internal sealed class ThemeEngineTestReport
    {
        internal string MainTitle;
        internal IntPtr MainHwnd;
        internal bool Ready;
        internal bool MainClosed;
        internal bool Shutdown;
        internal string Error;

        internal string LateButtonImmediateBack;
        internal string LateButtonBack;
        internal string LateButtonFore;
        internal string LateButtonFlatStyle;
        internal string LateButtonMouseOver;
        internal string LateButtonMouseDown;
        internal string LateButtonBorder;
        internal string LateTextBack;
        internal string LateTextBackAfterBlur;
        internal string LateTextFore;
        internal bool LateTextFocused;
        internal string LateRichSelectionBack;
        internal string LateRichSelectionColor;
        internal string LateComboBack;
        internal string LateComboFore;
        internal string LateComboFlatStyle;
        internal string LateLinkFore;
        internal string LateLinkColor;
        internal string LateLinkActiveColor;
        internal string LateLinkVisitedColor;
        internal string LateLinkDisabledColor;
        internal string DisabledButtonFore;
        internal bool DisabledButtonEnabled;
        internal string LatePanelBack;
        internal string LatePanelLabelBack;
        internal string LatePanelCheckBack;
        internal string LaterInPanelBack;
        internal string InitialButtonFore;

        internal IntPtr LateButtonHwnd;
        internal IntPtr LateTextHwnd;
        internal IntPtr LateComboHwnd;
        internal IntPtr LateLinkHwnd;
        internal IntPtr LateRichTextHwnd;
        internal IntPtr DisabledButtonHwnd;
        internal IntPtr LatePanelHwnd;
        internal IntPtr LatePanelLabelHwnd;
        internal IntPtr LatePanelCheckHwnd;
        internal IntPtr LaterInPanelHwnd;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("themeEngineTestMainTitle=" + MainTitle);
            builder.AppendLine("themeEngineTestMainHwnd=0x" + MainHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestReady=" + Ready);
            builder.AppendLine("themeEngineTestMainClosed=" + MainClosed);
            builder.AppendLine("themeEngineTestShutdown=" + Shutdown);
            builder.AppendLine("themeEngineTestError=" + (Error ?? string.Empty));
            builder.AppendLine("themeEngineTestLateButtonImmediateBack=" + LateButtonImmediateBack);
            builder.AppendLine("themeEngineTestLateButtonBack=" + LateButtonBack);
            builder.AppendLine("themeEngineTestLateButtonFore=" + LateButtonFore);
            builder.AppendLine("themeEngineTestLateButtonFlatStyle=" + LateButtonFlatStyle);
            builder.AppendLine("themeEngineTestLateButtonMouseOver=" + LateButtonMouseOver);
            builder.AppendLine("themeEngineTestLateButtonMouseDown=" + LateButtonMouseDown);
            builder.AppendLine("themeEngineTestLateButtonBorder=" + LateButtonBorder);
            builder.AppendLine("themeEngineTestLateTextBack=" + LateTextBack);
            builder.AppendLine("themeEngineTestLateTextBackAfterBlur=" + LateTextBackAfterBlur);
            builder.AppendLine("themeEngineTestLateTextFore=" + LateTextFore);
            builder.AppendLine("themeEngineTestLateTextFocused=" + LateTextFocused);
            builder.AppendLine("themeEngineTestLateRichSelectionBack=" + LateRichSelectionBack);
            builder.AppendLine("themeEngineTestLateRichSelectionColor=" + LateRichSelectionColor);
            builder.AppendLine("themeEngineTestLateComboBack=" + LateComboBack);
            builder.AppendLine("themeEngineTestLateComboFore=" + LateComboFore);
            builder.AppendLine("themeEngineTestLateComboFlatStyle=" + LateComboFlatStyle);
            builder.AppendLine("themeEngineTestLateLinkFore=" + LateLinkFore);
            builder.AppendLine("themeEngineTestLateLinkColor=" + LateLinkColor);
            builder.AppendLine("themeEngineTestLateLinkActiveColor=" + LateLinkActiveColor);
            builder.AppendLine("themeEngineTestLateLinkVisitedColor=" + LateLinkVisitedColor);
            builder.AppendLine("themeEngineTestLateLinkDisabledColor=" + LateLinkDisabledColor);
            builder.AppendLine("themeEngineTestDisabledButtonFore=" + DisabledButtonFore);
            builder.AppendLine("themeEngineTestDisabledButtonEnabled=" + DisabledButtonEnabled);
            builder.AppendLine("themeEngineTestLatePanelBack=" + LatePanelBack);
            builder.AppendLine("themeEngineTestLatePanelLabelBack=" + LatePanelLabelBack);
            builder.AppendLine("themeEngineTestLatePanelCheckBack=" + LatePanelCheckBack);
            builder.AppendLine("themeEngineTestLaterInPanelBack=" + LaterInPanelBack);
            builder.AppendLine("themeEngineTestInitialButtonFore=" + InitialButtonFore);
            builder.AppendLine("themeEngineTestLateButtonHwnd=0x" + LateButtonHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLateTextHwnd=0x" + LateTextHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLateComboHwnd=0x" + LateComboHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLateLinkHwnd=0x" + LateLinkHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLateRichTextHwnd=0x" + LateRichTextHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestDisabledButtonHwnd=0x" + DisabledButtonHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLatePanelHwnd=0x" + LatePanelHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLatePanelLabelHwnd=0x" + LatePanelLabelHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLatePanelCheckHwnd=0x" + LatePanelCheckHwnd.ToInt64().ToString("X"));
            builder.AppendLine("themeEngineTestLaterInPanelHwnd=0x" + LaterInPanelHwnd.ToInt64().ToString("X"));
            return builder.ToString();
        }
    }
}
